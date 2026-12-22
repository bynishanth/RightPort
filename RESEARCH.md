# RightPort — Deep Technical Research (`RESEARCH.md`)

**Date:** December 2026  
**Target Platform:** Windows 11 x64 (primary, tested on build 26300) and Windows 10 x64 (where supported)  
**Primary Test Hardware:** Lenovo IdeaPad Slim 3 (`83EM`), Intel Core i7-13620H, Intel UHD Graphics, 16 GB RAM, 512 GB NVMe SSD (`WD PC SN5000S`), Seagate Expansion 2 TB external HDD (`VID_0BC2&PID_2030`, UAS/`UASPStor`, exFAT `E:`).

---

## 1. Competitive Landscape & Feature Gap Analysis

| Application | Primary Strength | Key Limitations & User Pain Points | RightPort Opportunity |
| :--- | :--- | :--- | :--- |
| **Microsoft USBView** (`usbview.exe`) | Canonical WDK reference sample; raw descriptors, BOS, port connector properties, speed flags. | Developer sample UI; no history, no drive letter mapping, no notifications, doesn't persist window state or explain bottlenecks in plain English. | Use the same authoritative USB hub IOCTLs while presenting human-readable insights, history, and real-time notifications. |
| **Uwe Sieber's UsbTreeView** | Excellent Windows USB topology viewer, companion port linkage, drive letter correlation, safe removal/port restart. | Dense hex/descriptor trees overwhelm non-technical users; no proactive slow-connection alerts, no physical port diagram, no transfer-time estimator, no benchmarking. | Pair accurate topology/companion-port engineering with a calm PulseBar-style tray UX, physical port mapping, and fastest-port memory. |
| **NirSoft USBDeview** | Shows historical + currently connected USB devices; uninstall/disable controls. | Flat list with no hub/port tree topology; creates duplicate records per port for non-serialized devices; frequent AV heuristic false positives. | Event-driven topology tree + identity rules that never silently merge ambiguous devices without unique serial numbers. |
| **NirSoft USBLogView** | Lightweight arrival/removal event logger. | Only logs while running; flat events with zero speed diagnostics, topology, or recommendations. | Persistent SQLite connection timeline combined with stability analysis and weekly local reports. |
| **HWiNFO** | Deep system-wide sensors & hardware inventory. | Surface-level USB topology; not built for proactive slow-USB alerts, port mapping, or external drive comparison. | Purpose-built USB speed assistant focused strictly on ports, hubs, cables, and transfer outcomes. |
| **CrystalDiskMark** | Industry-standard synthetic storage throughput benchmark. | Completely blind to USB speed, hubs, or cables; writes large default test files causing SSD wear; cannot explain *why* a drive is slow. | Safe **read-only by default** benchmark with explicit write opt-in, sector-aligned unbuffered I/O, and live USB link context. |
| **CrystalDiskInfo** | Good S.M.A.R.T. health monitoring for internal drives. | USB S.M.A.R.T. pass-through often fails behind cheap USB-SATA/NVMe bridge chips; no USB negotiation diagnostics. | Transparent reporting of what Windows actually exposes without fabricating enclosure health data. |
| **Windows Device Manager** | Built-in driver troubleshooting & PnP status. | Shows *"This device is working properly"* even when a USB 3.x SSD runs at USB 2.0 (480 Mbps); no link speed, no history, no throughput. | Immediately answer *"Am I getting the best connection?"* on device plug-in. |
| **Windows Task Manager** | Built-in live Disk activity graph. | Confuses RAM write-cache bursts with real media throughput; *"100% Active Time"* measures latency/busyness, not bandwidth; no USB protocol awareness. | Device-level throughput monitor alongside verified negotiated USB link speed. |

### Recurring User Complaints Synthesized
1. *"My external SSD/HDD is painfully slow and Device Manager says it's working fine."*
2. *"Which USB-C or blue USB-A port on my laptop is actually the fast one?"*
3. *"I replaced my cable or used a hub and transfers tripled in duration without any warning."*
4. *"USBTreeView/USBView show tons of hex codes—I just want to know whether to move the plug."*
5. *"I don't want benchmark tools silently writing gigabytes to my SSD."*

---

## 2. Microsoft USBView Architecture & Official Windows USB APIs

Microsoft's open-source `usb/usbview` sample enumerates USB topology directly from user mode (no administrator privileges required for standard enumeration) using SetupAPI + `DeviceIoControl` against `FILE_DEVICE_USB` (`0x22`, `METHOD_BUFFERED`, `FILE_ANY_ACCESS`).

### Core Enumeration Pipeline
1. **Enumerate Host Controllers:** `SetupDiGetClassDevs` with `GUID_DEVINTERFACE_USB_HOST_CONTROLLER` (`{3ABF6F2D-71C4-462A-8A92-1E6861E6AF27}`).
2. **Open Root Hub Name:** Send `IOCTL_USB_GET_ROOT_HUB_NAME` (`CTL_CODE(0x22, 258, 0, 0) = 0x00220408`) to `\\.\` controller path, yielding the root hub symbolic link (opened with `\\.\` prefix).
3. **Query Hub Metadata:** Send `IOCTL_USB_GET_HUB_INFORMATION_EX` (`0x00220454`, func `277`) returning `USB_HUB_TYPE` (`UsbRootHub = 1`, `Usb20Hub = 2`, `Usb30Hub = 3`) and `HighestPortNumber`.
   - Fallback when older hubs reject `EX`: `IOCTL_USB_GET_NODE_INFORMATION` (`0x00220408`, func `258`).
4. **Enumerate Ports `1..HighestPortNumber`:**
   - `IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX` (`0x00220448`, func `274`, **`#pragma pack(1)`**, base size 35 bytes + `PipeList[NumberOfOpenPipes]` of 11 bytes each) → returns `DeviceDescriptor` (18 bytes: `bcdUSB`, `idVendor`, `idProduct`, `bDeviceClass`, `iManufacturer`, `iProduct`, `iSerialNumber`), `Speed` (`USB_DEVICE_SPEED`: 0=Low, 1=Full, 2=High, 3=SuperSpeed), `DeviceIsHub`, `ConnectionStatus`.
   - `IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX_V2` (`0x0022045C`, func `279`, 16-byte struct) → returns `SupportedUsbProtocols` (`Usb110=1`, `Usb200=2`, `Usb300=4`) and `USB_NODE_CONNECTION_INFORMATION_EX_V2_FLAGS`:
     - Bit 0: `DeviceIsOperatingAtSuperSpeedOrHigher`
     - Bit 1: `DeviceIsSuperSpeedCapableOrHigher`
     - Bit 2: `DeviceIsOperatingAtSuperSpeedPlusOrHigher`
     - Bit 3: `DeviceIsSuperSpeedPlusCapableOrHigher`
   - **Important:** When calling `EX_V2`, pass `SupportedUsbProtocols = Usb300` (or `0x07`) in the input buffer so Windows reports SuperSpeed/SuperSpeedPlus flags accurately.
   - `IOCTL_USB_GET_PORT_CONNECTOR_PROPERTIES` (`0x00220458`, func `278`) → returns `USB_PORT_PROPERTIES` bitfield:
     - Bit 0: `PortIsUserConnectable`
     - Bit 1: `PortIsDebugCapable`
     - Bit 2: `PortHasMultipleCompanions`
     - Bit 3: `PortConnectorIsTypeC`
     - Plus `CompanionIndex`, `CompanionPortNumber`, and `CompanionHubSymbolicLinkName`. Loop `CompanionIndex = 0, 1, ...` until `CompanionPortNumber == 0`.
   - `IOCTL_USB_GET_NODE_CONNECTION_DRIVERKEY_NAME` (`0x00220420`, func `264`) → correlates the hub port directly to the PnP devnode (`DEVPKEY_Device_Driver`) for exact `InstanceId`, `LocationPaths`, `FriendlyName`, `Manufacturer`, `BusReportedDeviceDesc`, `SafeRemovalRequired`, `CompatibleIds` (UAS `Prot_62` vs BOT `Prot_50`), and child nodes.
   - `IOCTL_USB_GET_DESCRIPTOR_FROM_NODE_CONNECTION` (`0x00220410`, func `260`) → reads BOS descriptor (`bDescriptorType = 0x0F`) and string descriptors (`0x03`). Parsing `USB_SUPERSPEEDPLUS_USB_DEVICE_CAPABILITY` (`0x0A`) reveals device-advertised Gen 2x1 (10 Gbps) / Gen 2x2 (20 Gbps) sublink speed attributes.
   - **Recursion:** If `DeviceIsHub != 0`, call `IOCTL_USB_GET_NODE_CONNECTION_NAME` (`0x00220414`, func `261`) to obtain the external hub's symbolic link and recurse.

### Storage & Drive Letter Correlation (USBSTOR **and** UASPStor)
Observed directly on the Lenovo IdeaPad Slim 3 test laptop: the Seagate Expansion 2 TB HDD binds via **`UASPStor` (`SCSIAdapter` class)**, *not* legacy `USBSTOR`. Therefore RightPort correlates storage devices by:
1. Walking PnP children from the USB devnode (`CM_Get_Child` / `CM_Get_Sibling`) to find `DiskDrive` nodes (handling both `USBSTOR` and `UASPStor`/`SCSIAdapter` hierarchies).
2. Enumerating `GUID_DEVINTERFACE_DISK` (`{53f56307-b6bf-11d0-94f2-00a0c91efb8b}`) and calling `IOCTL_STORAGE_GET_DEVICE_NUMBER` (`0x002D1080`) to obtain `DeviceNumber`.
3. Enumerating `GUID_DEVINTERFACE_VOLUME` (`{53f5630d-b6bf-11d0-94f2-00a0c91efb8b}`) and calling `IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS` (`0x00560000`) to map each `DiskNumber` to drive letters, filesystem, capacity, and free space.

### Real-Time Arrival / Removal & Safe Eject
- **`CM_Register_Notification`** (`CfgMgr32.dll`) subscribes to `GUID_DEVINTERFACE_USB_DEVICE` (`{A5DCBF10-6530-11D2-901F-00C04FB951ED}`) and `GUID_DEVINTERFACE_USB_HUB` (`{F18A0E88-C30C-11D0-8815-00A0C906BED8}`) — fully event-driven, zero polling loop.
- Arrival bursts (composite devices, hubs, delayed disk mount) are debounced (e.g., 450 ms coalescing window + delayed storage re-check) to avoid duplicate notifications and allow volume mounting to finish.
- **`CM_Request_Device_Eject`** performs documented safe removal and returns `PNP_VETO_TYPE` + `pszVetoName` so RightPort explains *why* Windows refused ejection without ever force-disconnecting a drive.

---

## 3. Critical Hardware & OS Limitations (Honesty Matrix)

| Property | Reliably Available in User Mode? | How Windows Exposes It / Limitation |
| :--- | :--- | :--- |
| **Negotiated Speed Category** (Low / Full / High / SuperSpeed / SuperSpeedPlus) | **Yes** | `EX` + `EX_V2` flags on USB hubs. Note: Windows does not always distinguish Gen 2x1 (10 Gbps) vs Gen 2x2 (20 Gbps) via `EX_V2` alone without controller/BOS hints. |
| **Device Capability (SS / SSP / BOS)** | **Yes** | `EX_V2` capability flags + BOS descriptor (`0x0F` / `0x0A`) + `bcdUSB` (never used alone for negotiated speed!). |
| **Port Protocol Capability & Type-C Connector** | **Yes** | `EX_V2.SupportedUsbProtocols` + `USB_PORT_PROPERTIES.PortConnectorIsTypeC` (note: Type-C shape **never** implies 10 Gbps / USB4!). |
| **Companion Ports (USB 2.0 ↔ USB 3.x)** | **Yes** | `IOCTL_USB_GET_PORT_CONNECTOR_PROPERTIES` `CompanionHubSymbolicLinkName` + `CompanionPortNumber` correlates both logical ports into one physical connector. |
| **Physical Left / Right / Rear Position** | **No (Reliable)** | ACPI `_PLD` (`DEVPKEY_Device_PhysicalDeviceLocation`) is often missing, vendor-specific, or incorrect across laptops. RightPort **never fabricates** left/right positions; users confirm physical slots via *Map My Ports*. |
| **Passive/Active USB Cable & E-Marker ID** | **No** | Passive cables have no chip. USB-C e-marker metadata is handled inside UCSI/TCPCI kernel drivers and is **not** exposed to standard Win32 user-mode APIs. Cable labels require user input (Connection Lab). |
| **USB4 / Thunderbolt Topology & Link Width** | **Partial** | Windows 11 `Usb4HostRouter.sys` / `Usb4ConnectionManager.sys` do **not** expose a public `GUID_DEVINTERFACE_USB4` user-mode interface. RightPort detects USB4/TB controllers via PCI PnP hardware/driver IDs (`USB4_MS_CM`, Thunderbolt class/description) and surfaces `"USB4 / Thunderbolt controller detected"` only when directly verified; otherwise reports the USB 3.x tunneled link speed or `"Unknown"`. |
| **Unrelated Explorer Transfer Progress** | **No** | Windows does not expose Explorer's internal copy-dialog total byte count/ETA to third-party apps. RightPort's Activity Monitor shows true device-level read/write MB/s and only shows progress % / ETA during RightPort's own benchmarks. |
| **Raw Media vs Cached Speed** | **Yes (with unbuffered I/O)** | `FILE_FLAG_NO_BUFFERING` (plus `FILE_FLAG_WRITE_THROUGH` for writes) with `VirtualAlloc` 4K-aligned buffers bypasses the Windows Cache Manager to measure real device throughput rather than RAM cache bursts. |
| **USB-to-SATA/NVMe S.M.A.R.T.** | **Bridge-dependent** | Many USB enclosures block pass-through. RightPort never assumes enclosure health is good when unavailable. |

---

## 4. Five Concepts RightPort Never Confuses

1. **Device Capability** (e.g., drive supports SuperSpeed / USB 3.2 Gen 1)
2. **Port Capability** (e.g., root hub port supports `Usb110 | Usb200 | Usb300`)
3. **Negotiated Connection Speed** (e.g., currently linked at High Speed / USB 2.0)
4. **Theoretical Bandwidth** (e.g., 480 Mbps signaling / ~5 Gbps encoding ceiling — never used alone for transfer ETAs)
5. **Measured Storage Transfer Performance** (e.g., 126 MB/s sequential read measured via unbuffered I/O)

---

## 5. Technology Selection

- **C# / .NET 10 LTS** (`net10.0-windows`, SDK `10.0.405` installed locally) — fast startup, low memory footprint, modern `LibraryImport`/Span/nullable safety.
- **WPF + MVVM (`CommunityToolkit.Mvvm` 8.4.2)** — native Windows rendering, crisp DirectWrite typography, low idle RAM (~35–60 MB), zero Chromium/WebView2 bloat.
- **SQLite (`Microsoft.Data.Sqlite` 10.0.10)** — WAL mode, local-only `%LOCALAPPDATA%\RightPort\rightport.db`, parameterized queries, zero cloud/network.
- **Native WPF `DrawingVisual` / `StreamGeometry` Charts** — zero external charting bloat; pauses rendering completely when hidden.
- **Native `System.Windows.Forms.NotifyIcon` (inbox WindowsDesktop)** — rock-solid DPI & Explorer restart support without third-party tray packages, paired with custom dark/light WPF popups.
- **xUnit** — automated verification of engines, classifiers, correlation, estimator, SQLite persistence, cancellation, and P/Invoke struct layouts.

---

## 6. Primary Sources Consulted

- Microsoft Learn — `USB_NODE_CONNECTION_INFORMATION_EX_V2` & `_V2_FLAGS`: `https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/usbioctl/`
- Microsoft Learn — `IOCTL_USB_GET_PORT_CONNECTOR_PROPERTIES` & `USB_PORT_PROPERTIES`
- Microsoft Learn — `CM_Register_Notification` & `CM_Request_Device_Eject`
- Microsoft Learn — `DEVPKEY_Device_LocationPaths` & `DEVPKEY_Device_SafeRemovalRequired`
- Microsoft Learn — USB4 Connection Manager / Settings / ETW providers (`{575BA31F-2B45-58C2-64FD-F5DC757B6137}`, `{AE795D36-2B11-5EFB-C7E0-5D552BC55D6C}`)
- Microsoft Learn — `FILE_FLAG_NO_BUFFERING` and `FILE_FLAG_WRITE_THROUGH` buffering constraints
- Uwe Sieber — USB Device Tree Viewer (`https://www.uwe-sieber.de/usbtreeview_e.html`)
- NirSoft — USBDeview & USBLogView documentation
- Verified locally on Lenovo IdeaPad Slim 3 `83EM` (Windows 11 Build `26300`) with live Seagate Expansion 2 TB HDD (`VID_0BC2&PID_2030`, `UASPStor`, `ACPI(_SB_)#ACPI(PC00)#ACPI(XHCI)#ACPI(RHUB)#ACPI(SS01)`).
