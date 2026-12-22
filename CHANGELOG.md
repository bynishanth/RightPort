# Changelog

All notable changes to RightPort are documented in this file.

## [1.0.0] — 2026-12-22

### Added
- Native Windows 11/10 x64 desktop application built with C#, .NET 10 LTS, WPF, and MVVM (zero Chromium/Electron bloat).
- Genuine USBView-grade hardware enumeration via SetupAPI, Configuration Manager API, and USB Hub IOCTLs (`EX`, `EX_V2`, `HUB_INFORMATION_EX`, `PORT_CONNECTOR_PROPERTIES`, `DRIVERKEY_NAME`, BOS & string descriptors).
- Full USBSTOR + UASPStor (`SCSIAdapter`) volume & drive-letter correlation.
- Event-driven USB arrival/removal monitoring via `CM_Register_Notification` with debouncing.
- Strictly separated speed concepts: negotiated speed, device capability, port capability, verified signaling, and measured storage throughput.
- Companion port correlation (USB 2.0 ↔ USB 3.x union-find merge into canonical physical ports).
- Explainable offline bottleneck engine with Evidence, Explanation, Confidence level, and guided troubleshooting steps.
- Signature PulseBar-style tray notifications (Green/Amber/Red/Blue/Grey) with deduplication, Silent Mode, Gaming Mode, and smart suppression for ordinary USB 2.0 mice/keyboards.
- Interactive Visual Port Map (`Laptop`, `Desktop Tower`, `Mini PC`, `Docking Station`, `Custom`) with guided *Map My Ports* wizard and Port Finder pulsing highlights.
- Fastest Port Memory & Connection Lab cable/hub comparison with variance/meaningfulness checks.
- Safe Speed Test (read-only default, explicit write opt-in, `VirtualAlloc` 4 KB-aligned unbuffered + write-through I/O, integrity check, instant cancellation, temp-only cleanup).
- Smart Transfer Time Estimator & Time Saved Calculator (metadata-only folder inspection; never reads file contents).
- Optional Live USB Activity Monitor widget near taskbar (device-level PerformanceCounters stopped completely when hidden).
- Device Passport, USB Topology Explorer, Connection Stability Analysis, Weekly USB Report (`.md` export), one-click documented Safe Eject (`CM_Request_Device_EjectW`), and redacted PNG Benchmark Card export.
- Local offline SQLite WAL storage with salted SHA-256 device identity hashing, per-device forget, JSON export, clear history, and delete-all-data controls.
- Original RightPort logo (`assets/logo.svg`, `assets/logo-256.png`, multi-resolution `assets/rightport.ico`).
- System tray integration, customizable global hotkey (`Ctrl+Shift+U`), optional per-user launch at startup, Dark/Light Fluent themes, and Reduced Motion support.
- Self-contained `win-x64` portable build script, Inno Setup installer script, and GitHub Actions CI workflow.
