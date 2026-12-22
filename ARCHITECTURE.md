# RightPort — Architecture & Implementation Plan (`ARCHITECTURE.md`)

**Tagline:** *"Right device. Right port. Maximum speed."*

## 1. High-Level Architecture

```mermaid
flowchart TD
    subgraph OS["Windows 11 / 10 Native Layer"]
        CFG["CfgMgr32 (CM_Register_Notification, CM_Get_Child, CM_Request_Device_Eject)"]
        SETUP["SetupAPI (Host Controllers, Disks, Volumes, DEVPKEYs)"]
        IOCTL["USB Hub & Storage IOCTLs (EX, EX_V2, PORT_CONNECTOR_PROPERTIES, BOS, UAS)"]
        PERF["Unbuffered File I/O (VirtualAlloc 4K) & Disk Perf Counters"]
    end

    subgraph WIN["RightPort.Windows"]
        ENUM["WindowsUsbEnumerator"]
        MON["WindowsUsbEventMonitor (Debounced)"]
        EJECT["WindowsSafeEjectService"]
        DISK["WindowsDiskThroughputMonitor"]
        UIO["WindowsUnbufferedFileIO"]
        VID["Offline VID Vendor Lookup"]
    end

    subgraph CORE["RightPort.Core"]
        ID["DeviceIdentityService (Salted SHA-256)"]
        CLS["UsbSpeedClassifier & DeviceClassifier"]
        COMP["CompanionPortCorrelator"]
        BOT["BottleneckEngine (Explainable Diagnostics)"]
        MEM["FastestPortMemoryService"]
        POL["NotificationPolicyService"]
        EST["TransferEstimatorService"]
        BENCH["StorageBenchmarkEngine"]
        LAB["ConnectionLabService"]
        STAB["StabilityAnalyzer & WeeklyReportService"]
        DB["RightPortDatabase (SQLite WAL)"]
    end

    subgraph APP["RightPort.App (WPF + MVVM)"]
        SHELL["MainWindow + 8 Views"]
        TRAY["System Tray + TrayPopupWindow"]
        TOAST["PulseBar NotificationPopup"]
        WIDGET["Optional Live Activity Widget"]
        CHART["Native StreamGeometry Charts"]
        MAP["Interactive Physical Port Map"]
        CARD["PNG Performance Card Exporter (Redacted)"]
    end

    CFG --> MON
    SETUP --> ENUM
    IOCTL --> ENUM
    CFG --> EJECT
    PERF --> DISK
    PERF --> UIO

    MON --> SHELL
    ENUM --> COMP
    ENUM --> CLS
    ENUM --> ID
    VID --> ENUM
    UIO --> BENCH

    COMP --> MEM
    CLS --> BOT
    MEM --> BOT
    BOT --> POL
    MEM --> EST
    BENCH --> LAB
    BENCH --> DB
    DB --> STAB
    DB --> MEM
    DB --> EST

    POL --> TOAST
    SHELL --> TRAY
    DISK --> WIDGET
    BENCH --> CHART
    BENCH --> CARD
    COMP --> MAP
```

## 2. Project Modules

| Project | Target | Responsibility |
| :--- | :--- | :--- |
| `src/RightPort.Core` | `net10.0` | Pure domain models, classifiers, companion-port correlator, diagnostic engine, fastest-port memory, transfer estimator, benchmark engine, Connection Lab statistics, stability analysis, weekly reports, SQLite WAL repository. Fully unit-testable without hardware. |
| `src/RightPort.Windows` | `net10.0-windows` | Win32 P/Invoke (`NativeMethods.cs` with `Pack=1` verified layouts), `WindowsUsbEnumerator`, `WindowsUsbEventMonitor`, `WindowsSafeEjectService`, `WindowsDiskThroughputMonitor`, `WindowsUnbufferedFileIO`, `WindowsStartupService`, offline USB VID database. |
| `src/RightPort.App` | `net10.0-windows` | Native WPF desktop client (`UseWPF` + `UseWindowsForms` strictly for inbox `NotifyIcon`), dark/light Fluent design system, 8 main views, PulseBar toast notifications, left-click tray overview, taskbar-adjacent live widget, Port Map canvas, custom vector icons, redacted PNG share card. |
| `tests/RightPort.Tests` | `net10.0-windows` | xUnit test suite covering speed classification, companion port correlation, device identity ambiguity safety, bottleneck diagnostics, notification policy, transfer estimator, benchmark cancellation/safety, SQLite privacy/CRUD, and Win32 struct size/offset assertions. |

## 3. Data & Privacy Architecture

- Storage location: `%LOCALAPPDATA%\RightPort\rightport.db` (SQLite WAL mode) and `%LOCALAPPDATA%\RightPort\settings.json`.
- Zero network code paths: no HTTP clients, no telemetry SDKs, no cloud sync, no external APIs.
- Raw USB serial numbers are **never** stored in plaintext or displayed in shareable PNG cards. Identity hashes use a locally generated 256-bit random salt (`salt.bin`). Devices without unique serials receive an ambiguous identity key scoped with location/instance metadata so two identical drives are never silently merged.

## 4. Performance Engineering

- Idle background mode: event-driven `CM_Register_Notification` (no polling threads).
- Disk throughput monitor runs **only** while the Live Activity Widget or Speed Test view is visible.
- Native `DrawingVisual`/`StreamGeometry` graphs stop frame updates when hidden or minimized to tray.
- Batched SQLite transactions, debounced arrival coalescing (450 ms + delayed storage settle check), proper `SafeHandle` disposal.
- Performance budgets measured in Release mode and documented in `BENCHMARKS.md`.

## 5. Development Checklist

- [x] Phase 0 research (`RESEARCH.md`), real hardware inspection (Lenovo IdeaPad Slim 3 `83EM` + Seagate Expansion 2 TB), architecture plan (`ARCHITECTURE.md`)
- [x] Solution scaffold, original SVG/ICO/PNG logo, Dark/Light Fluent design system
- [x] `RightPort.Core` domain models, engines, SQLite WAL repository
- [x] `RightPort.Windows` genuine USBView-grade P/Invoke enumeration, event monitor, safe eject, unbuffered I/O, disk throughput monitor
- [x] `RightPort.App` 8 main views, interactive Port Map & *Map My Ports* wizard, PulseBar notification popup, Tray overview, Live Activity Widget, Global Hotkey, Performance Card PNG exporter
- [x] `RightPort.Tests` comprehensive xUnit suite (10/10 passing)
- [x] Real hardware validation against Windows PnP & Seagate Expansion HDD (`UASPStor`, `E:`, SuperSpeed 5 Gbps)
- [x] Live screenshot capture & visual quality inspection/polish
- [x] Self-contained win-x64 publish, portable ZIP, Inno Setup script, GitHub Actions CI workflow, complete documentation suite
